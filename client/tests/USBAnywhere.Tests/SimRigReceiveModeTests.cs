using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests
{
    public class SimRigReceiveModeTests
    {
        [Theory]
        [InlineData("346e:0002", "MOZA R9 Wheel Base")]
        [InlineData("3416:0301", "Cammus C5 Direct Drive")]
        [InlineData("231d:0200", "VKBsim Gladiator NXT EVO")]
        [InlineData("3344:01f8", "VIRPIL Controls VPC MongoosT-50CM3")]
        [InlineData("4098:be62", "WINWING Orion2 Throttle Base")]
        [InlineData("06a3:0763", "Saitek Pro Flight Rudder Pedals")]
        [InlineData("294b:1900", "Honeycomb Alpha Flight Controls")]
        public void IsInteractiveOrIsochronousDevice_SimRigVids_ReturnsTrueAndForcesLowLatency(
            string hardwareId,
            string description)
        {
            Assert.True(UsbipService.IsInteractiveOrIsochronousDevice(description, hardwareId));
            Assert.Equal("low-latency", UsbipService.ResolveEffectiveReceiveMode("zero-copy", description, hardwareId));
        }

        [Theory]
        [InlineData("Custom Direct Drive Racing Wheel")]
        [InlineData("Generic HOTAS Throttle Quadrant")]
        [InlineData("USB Flight Yoke")]
        [InlineData("USB Rudder Pedals")]
        [InlineData("Virpil Control Panel")]
        [InlineData("Winwing F16EX Stick")]
        [InlineData("VKB Gunfighter Mk.IV")]
        [InlineData("Moza CRP2 Pedals")]
        [InlineData("Cammus GT1 Base")]
        public void IsInteractiveOrIsochronousDevice_SimRigKeywords_ReturnsTrue(string description)
        {
            Assert.True(UsbipService.IsInteractiveOrIsochronousDevice(description, "dead:beef"));
            Assert.Equal("low-latency", UsbipService.ResolveEffectiveReceiveMode("zero-copy", description, "dead:beef"));
        }

        [Fact]
        public void IsInteractiveOrIsochronousDevice_MassStorage_ReturnsFalseAndPreservesZeroCopy()
        {
            const string hardwareId = "0781:5583";
            const string description = "SanDisk Ultra USB 3.0";

            Assert.False(UsbipService.IsInteractiveOrIsochronousDevice(description, hardwareId));
            Assert.Equal("zero-copy", UsbipService.ResolveEffectiveReceiveMode("zero-copy", description, hardwareId));
        }
    }
}
