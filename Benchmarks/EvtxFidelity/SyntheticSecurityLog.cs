using System.Text;
using EventViewerX.Portability.Tests;

/// <summary>Creates a large Security log with invented sign-ins, so that a comparison needs no real event log.</summary>
internal static class SyntheticSecurityLog {
    private const int MaximumChunkBytes = 64 * 1024;
    // Every record is smaller than this.
    private const int ReservedRecordBytes = 1400;
    private const byte Text = 0x01, UInt8 = 0x04, UInt16 = 0x06, UInt32 = 0x08, UInt64 = 0x0A;
    private const byte Identifier = 0x0F, FileTime = 0x11, Sid = 0x13, Hex64 = 0x15;

    private static readonly (string Name, byte Type)[] Fields = [
        ("SubjectUserSid", Sid), ("SubjectUserName", Text), ("SubjectDomainName", Text), ("SubjectLogonId", Hex64),
        ("TargetUserSid", Sid), ("TargetUserName", Text), ("TargetDomainName", Text), ("TargetLogonId", Hex64),
        ("LogonType", UInt32), ("LogonProcessName", Text), ("AuthenticationPackageName", Text), ("WorkstationName", Text),
        ("LogonGuid", Identifier), ("TransmittedServices", Text), ("LmPackageName", Text), ("KeyLength", UInt32),
        ("ProcessId", Hex64), ("ProcessName", Text), ("IpAddress", Text), ("IpPort", Text), ("ImpersonationLevel", Text),
        ("RestrictedAdminMode", Text), ("TargetOutboundUserName", Text), ("TargetOutboundDomainName", Text),
        ("VirtualAccount", Text), ("TargetLinkedLogonId", Hex64), ("ElevatedToken", Text)
    ];

    internal static void Write(string path, int records) {
        var file = new SyntheticEvtx();
        uint template = 0;
        for (int number = 1; number <= records; number++) {
            if (template != 0 && file.Position + ReservedRecordBytes > MaximumChunkBytes) {
                file.EndChunk();
                template = 0;
            }
            (byte, byte[])[] values = CreateValues(number);
            file.AddRecord(record => {
                record.Fragment();
                if (template == 0) {
                    template = record.Position + 10;
                    record.TemplateInstance(DefineEvent, values);
                } else {
                    record.TemplateReference(template).Values(values);
                }
            });
        }
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // An interrupted run must not leave a file that the next run takes for a complete one.
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try {
            File.WriteAllBytes(temporary, file.ToArray());
            File.Move(temporary, path);
        } finally {
            File.Delete(temporary);
        }
    }

    private static void DefineEvent(SyntheticEvtx definition) => definition.Element("Event", root => root
        .Element("System", system => system
            .Element("Provider", null, [
                ("Name", value => value.Text("Microsoft-Windows-Security-Auditing")),
                ("Guid", value => value.Text("{54849625-5478-4994-a5ba-3e3b0328c30d}"))])
            .Element("EventID", value => value.Substitution(0, UInt16))
            .Element("Version", value => value.Substitution(1, UInt8))
            .Element("Level", value => value.Substitution(2, UInt8))
            .Element("Task", value => value.Substitution(3, UInt16))
            .Element("Opcode", value => value.Substitution(4, UInt8))
            .Element("Keywords", value => value.Substitution(5, Hex64))
            .Element("TimeCreated", null, [("SystemTime", value => value.Substitution(6, FileTime))])
            .Element("EventRecordID", value => value.Substitution(7, UInt64))
            .Element("Correlation", null, [("ActivityID", value => value.Substitution(8, Identifier, optional: true))])
            .Element("Execution", null, [
                ("ProcessID", value => value.Substitution(9, UInt32)),
                ("ThreadID", value => value.Substitution(10, UInt32))])
            .Element("Channel", value => value.Text("Security"))
            .Element("Computer", value => value.Text("dc01.example.test"))
            .Element("Security"))
        .Element("EventData", data => {
            for (int index = 0; index < Fields.Length; index++) {
                (string name, byte type) = Fields[index];
                var slot = (ushort)(11 + index);
                data.Element("Data", value => value.Substitution(slot, type), [("Name", value => value.Text(name))]);
            }
        }), [("xmlns", value => value.Text("http://schemas.microsoft.com/win/2004/08/events/event"))]);

    private static (byte, byte[])[] CreateValues(int number) {
        bool failed = number % 5 == 0;
        byte[] identifier = new byte[16];
        BitConverter.GetBytes(number * 7919).CopyTo(identifier, 0);
        DateTime time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(number).AddTicks(number);
        return [
            (UInt16, BitConverter.GetBytes((ushort)(failed ? 4625 : 4624))), (UInt8, [2]), (UInt8, [(byte)(failed ? 2 : 0)]),
            (UInt16, BitConverter.GetBytes((ushort)12544)), (UInt8, [0]), (Hex64, BitConverter.GetBytes(0x8020000000000000)),
            (FileTime, BitConverter.GetBytes(time.ToFileTimeUtc())), (UInt64, BitConverter.GetBytes((ulong)number)),
            (Identifier, identifier), (UInt32, BitConverter.GetBytes(820u)), (UInt32, BitConverter.GetBytes((uint)(1000 + number % 50))),
            (Sid, CreateSid(1000)), Of("DC01$"), Of("EXAMPLE"), (Hex64, BitConverter.GetBytes(0x3E7UL)),
            (Sid, CreateSid((uint)(1100 + number % 500))), Of($"user{number % 500}"), Of("EXAMPLE"),
            (Hex64, BitConverter.GetBytes(0x100000UL + (ulong)number * 13)), (UInt32, BitConverter.GetBytes(3u)),
            Of("Kerberos"), Of("Kerberos"), Of($"WS{number % 300}"), (Identifier, identifier), Of("-"), Of("-"),
            (UInt32, BitConverter.GetBytes(0u)), (Hex64, BitConverter.GetBytes((ulong)(number % 4096))),
            Of(@"C:\Windows\System32\lsass.exe"), Of($"10.0.{number % 200}.{number % 250}"), Of($"{49152 + number % 16000}"),
            Of("%%1833"), Of("-"), Of("-"), Of("-"), Of("%%1843"), (Hex64, BitConverter.GetBytes(0UL)), Of("%%1842")
        ];

        static (byte, byte[]) Of(string value) => (Text, Encoding.Unicode.GetBytes(value));
    }

    private static byte[] CreateSid(uint relativeId) => [
        1, 5, 0, 0, 0, 0, 0, 5,
        .. new uint[] { 21, 1111111111, 2222222222, 3333333333, relativeId }.SelectMany(BitConverter.GetBytes)
    ];
}
