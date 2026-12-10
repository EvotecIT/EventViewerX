using System.ComponentModel;
using Xunit;

namespace EventViewerX.Tests {
    public class TestAuditPolicyReader {
        // Reading audit policy needs a privilege a normal user doesn't hold. Whichever way the call goes, a failure must
        // carry the Windows error that caused it, not a crash from reading a policy buffer that was never returned.
        [Fact]
        public void AFailedReadReportsTheWindowsError() {
            var result = Assert.Single(AuditPolicyReader.Query(new[] { new Guid("0cce921d-69ae-11d9-bed3-505054503030") }));

            if (result.Succeeded) {
                Assert.Null(result.Message);
                return;
            }
            Assert.NotEqual(0, result.ErrorCode);
            Assert.Equal(new Win32Exception(result.ErrorCode).Message, result.Message);
        }
    }
}
