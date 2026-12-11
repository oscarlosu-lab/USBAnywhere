// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

namespace USBAnywhere.Services.Interfaces;

public interface IUsbIdsService
{
    bool IsLoaded { get; }
    Task LoadFromFileAsync(string filePath);
    string GetVendor(string vendorId);
    string GetProduct(string vendorId, string productId);
    string GetDeviceName(string vendorId, string productId);  // alias → GetDeviceDescription
    string GetVendorName(string vendorId);                     // alias → GetVendor
    string GetDeviceDescription(string vendorId, string productId);
    string? GetCustomName(string vendorId, string productId);
    void SetCustomName(string vendorId, string productId, string name);
    void LoadCustomNames(Dictionary<string, string>? names);

    /// <summary>
    /// Resolve a display name: custom name, usb.ids, usb.ids.extra, then the device's own
    /// iManufacturer/iProduct string descriptors (as reported by the server), then Unknown.
    /// </summary>
    string ResolveDeviceName(string vendorId, string productId, string? descriptorManufacturer, string? descriptorProduct)
        => GetDeviceDescription(vendorId, productId);
}
