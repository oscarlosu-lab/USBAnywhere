using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>
/// Name resolution chain: usb.ids -> usb.ids.extra -> iManufacturer/iProduct descriptors -> Unknown.
/// </summary>
public sealed class UsbIdsFallbackTests : IDisposable
{
    private readonly string _dir;
    private readonly string _usbIds;
    private readonly string _extra;

    public UsbIdsFallbackTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "usbids-fallback-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _usbIds = Path.Combine(_dir, "usb.ids");
        _extra = Path.Combine(_dir, "usb.ids.extra");
        File.WriteAllText(_usbIds,
            "# Version: test\n" +
            "1111  Official Vendor\n" +
            "\t0001  Official Product\n" +
            "\t\t00  interface line must be ignored\n" +
            "2222  Vendor Only In usb.ids\n" +
            "C 03  Human Interface Device\n" +
            "\t01  Boot Interface Subclass\n");
        File.WriteAllText(_extra,
            "# usb.ids.extra\n" +
            "1111  Extra Must Not Override Vendor\n" +
            "\t0001  Extra Must Not Override Product\n" +
            "\t0002  Extra Product\n" +
            "3333  Extra Vendor\n" +
            "\t0003  Extra Vendor Product\n" +
            "4444  Unknown vendor\n" +
            "\t0004  Product Of Unnamed Vendor\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private UsbIdsService Create(bool withExtra = true) =>
        new(_usbIds, withExtra ? _extra : null, loadBuiltIn: false);

    [Fact]
    public void UsbIds_HasPriorityOverExtra()
    {
        var svc = Create();
        Assert.Equal("Official Vendor", svc.GetVendor("1111"));
        Assert.Equal("Official Product", svc.GetProduct("1111", "0001"));
        Assert.Equal("Official Vendor : Official Product",
            svc.ResolveDeviceName("1111", "0001", "Descriptor Mfg", "Descriptor Product"));
    }

    [Fact]
    public void Extra_FillsMissingProductAndVendor()
    {
        var svc = Create();
        Assert.Equal("Extra Product", svc.GetProduct("1111", "0002"));
        Assert.Equal("Extra Vendor", svc.GetVendor("0x3333"));
        Assert.Equal("Extra Vendor : Extra Vendor Product", svc.GetDeviceDescription("3333", "0003"));
        Assert.Equal("Official Vendor : Extra Product", svc.ResolveDeviceName("1111", "0002", "Desc", "Desc Product"));
    }

    [Fact]
    public void Extra_PlaceholderVendorLineIsNotUsedAsName()
    {
        var svc = Create();
        Assert.Equal("Unknown (4444)", svc.GetVendor("4444"));
        Assert.Equal("Product Of Unnamed Vendor", svc.GetProduct("4444", "0004"));
        Assert.Equal("Descriptor Mfg : Product Of Unnamed Vendor",
            svc.ResolveDeviceName("4444", "0004", "Descriptor Mfg", null));
        Assert.Equal("Product Of Unnamed Vendor (4444:0004)", svc.GetDeviceDescription("4444", "0004"));
    }

    [Fact]
    public void Descriptor_UsedOnlyAfterUsbIdsAndExtraMiss()
    {
        var svc = Create();
        Assert.Equal("Vendor Only In usb.ids : Gadget 3000", svc.ResolveDeviceName("2222", "0009", "Ignored Mfg", "Gadget 3000"));
        Assert.Equal("ACME Corp : Gadget 3000", svc.ResolveDeviceName("5555", "0001", "ACME Corp", "Gadget 3000"));
        Assert.Equal("Gadget 3000 (5555:0001)", svc.ResolveDeviceName("5555", "0001", "  ", "Gadget 3000"));
        Assert.Equal("ACME Corp (5555:0001)", svc.ResolveDeviceName("5555", "0001", "ACME Corp", null));
    }

    [Fact]
    public void AllSourcesMissing_FallsBackToUnknown()
    {
        var svc = Create();
        Assert.Equal("Unknown (5555)", svc.GetVendor("5555"));
        Assert.Equal("Unknown (5555:0001)", svc.GetProduct("5555", "0001"));
        Assert.Equal("USB Device (5555:0001)", svc.ResolveDeviceName("5555", "0001", null, null));
        Assert.Equal("USB Device (5555:0001)", svc.GetDeviceDescription("5555", "0001"));
    }

    [Fact]
    public void WithoutExtraFile_BehavesLikeBefore()
    {
        var svc = Create(withExtra: false);
        Assert.Equal("Unknown (1111:0002)", svc.GetProduct("1111", "0002"));
        Assert.Equal("Official Vendor (1111:0002)", svc.GetDeviceDescription("1111", "0002"));
        Assert.Equal(0, svc.ExtraProductCount);
    }

    [Fact]
    public void CustomName_StillWinsOverEverything()
    {
        var svc = Create();
        svc.SetCustomName("1111", "0001", "My Device");
        Assert.Equal("My Device", svc.ResolveDeviceName("1111", "0001", "Mfg", "Prod"));
    }

    [Theory]
    [InlineData("  Gadget\r\n\t3000  ", "Gadget 3000")]
    [InlineData("Bad\u0000Chars\u001b", "BadChars")]
    [InlineData("\u0007", null)]
    [InlineData(null, null)]
    public void SanitizeDescriptor_StripsControlCharacters(string? input, string? expected)
    {
        Assert.Equal(expected, UsbIdsService.SanitizeDescriptor(input));
    }

    [Fact]
    public void SanitizeDescriptor_BoundsLength()
    {
        var clean = UsbIdsService.SanitizeDescriptor(new string('A', 500));
        Assert.NotNull(clean);
        Assert.Equal(UsbIdsService.MaxDescriptorLength, clean!.Length);
    }

    [Fact]
    public void BundledExtraFile_IsDeployedAndNeverOverridesUsbIds()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var extraPath = Path.Combine(baseDir, UsbIdsService.ExtraFileName);
        Assert.True(File.Exists(extraPath), "usb.ids.extra must be copied next to usb.ids");

        var svc = new UsbIdsService();
        Assert.True(svc.ExtraProductCount > 0);
        Assert.True(svc.ExtraVendorCount > 0);

        var official = new UsbIdsService(Path.Combine(baseDir, "usb.ids"), null, loadBuiltIn: false);
        var extraOnly = new UsbIdsService(null, extraPath, loadBuiltIn: false);
        Assert.Equal("Logitech, Inc.", svc.GetVendor("046d"));
        Assert.Equal(official.GetProduct("046d", "c52b"), svc.GetProduct("046d", "c52b"));
        Assert.True(extraOnly.ExtraProductCount > 0);
    }

    [Fact]
    public void ApplyDescriptorNames_ReadsTopLevelMapForUsbipListedDevices()
    {
        using var doc = JsonDocument.Parse("""
            {"status":"OK",
             "devices":["1-1 : unknown vendor : unknown product (5555:0001)"],
             "descriptor_names":{"1-1":{"manufacturer":"ACME\u0007 Corp","product":"Gadget 3000"},
                                 "9-9":{"manufacturer":"Nobody","product":"Missing"}}}
            """);
        var devices = new List<UsbDevice>
        {
            new() { BusId = "1-1", HardwareId = "5555:0001", Description = "unknown vendor : unknown product" },
            new() { BusId = "2-1", HardwareId = "1111:0001", Description = "Something" }
        };

        Assert.Equal(1, UsbipService.ApplyDescriptorNames(doc.RootElement, devices));
        Assert.Equal("ACME Corp", devices[0].DescriptorManufacturer);
        Assert.Equal("Gadget 3000", devices[0].DescriptorProduct);
        Assert.Equal(string.Empty, devices[1].DescriptorProduct);
    }

    [Fact]
    public void ApplyDescriptorNames_ReadsPerObjectFields()
    {
        using var doc = JsonDocument.Parse("""
            {"devices":[{"busid":"1-2","vid":"5555","pid":"0002","description":"USB Device",
                         "manufacturer":"Maker","product":"Widget"}]}
            """);
        var devices = new List<UsbDevice> { new() { BusId = "1-2", HardwareId = "5555:0002" } };

        Assert.Equal(1, UsbipService.ApplyDescriptorNames(doc.RootElement, devices));
        Assert.Equal("Maker", devices[0].DescriptorManufacturer);
        Assert.Equal("Widget", devices[0].DescriptorProduct);
    }

    [Fact]
    public void ApplyDescriptorNames_LegacyServerReplyIsIgnored()
    {
        using var doc = JsonDocument.Parse("""{"status":"OK","devices":["1-1 : Foo (1111:0001)"]}""");
        var devices = new List<UsbDevice> { new() { BusId = "1-1", HardwareId = "1111:0001" } };

        Assert.Equal(0, UsbipService.ApplyDescriptorNames(doc.RootElement, devices));
        Assert.Equal(string.Empty, devices[0].DescriptorManufacturer);
    }

    [Fact]
    public void Interface_DefaultResolveDeviceName_KeepsOldImplementationsWorking()
    {
        IUsbIdsService svc = Create();
        Assert.Equal("Extra Vendor : Extra Vendor Product", svc.ResolveDeviceName("3333", "0003", null, null));
    }
}
