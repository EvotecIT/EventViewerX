using System.Runtime.InteropServices;
using System.Security.Principal;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestWindowsEventRepeatedValues {
    [Fact]
    public void ReturnsTheRightValueWhenManyShareASlot() {
        var values = new WindowsEventRepeatedValues();
        for (int round = 0; round < 2; round++) {
            for (int number = 0; number < 500; number++) {
                string text = "Provider " + number;
                IntPtr pointer = Marshal.StringToHGlobalUni(text);
                var sid = new SecurityIdentifier("S-1-5-21-1-2-3-" + number);
                var bytes = new byte[sid.BinaryLength];
                sid.GetBinaryForm(bytes, 0);
                IntPtr sidPointer = Marshal.AllocHGlobal(bytes.Length);
                try {
                    Marshal.Copy(bytes, 0, sidPointer, bytes.Length);

                    Assert.Equal(text, values.GetText(pointer));
                    Assert.Equal(sid, values.GetSid(sidPointer));
                } finally {
                    Marshal.FreeHGlobal(pointer);
                    Marshal.FreeHGlobal(sidPointer);
                }
            }
        }
    }
}
