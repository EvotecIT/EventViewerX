using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace EventViewerX.Native;

/// <summary>Asks a computer's RPC endpoint mapper (TCP 135) where its event log service listens.</summary>
internal static class RpcEndpointMapper {
    internal const int Port = 135;
    private const int TimeoutMs = 2500;
    private const int HeaderLength = 16;
    private const ushort MaxFragment = 5840;
    private static readonly Guid Mapper = new("e1af8308-5d1f-11c9-91a4-08002b14a0fa");
    private static readonly Guid Ndr = new("8a885d04-1ceb-11c9-9fe8-08002b104860");
    private static readonly Guid EventLogInterface = new("f6beaff7-1e19-4fbb-9f8f-b89e2018337c");

    private enum Packet : byte { Request = 0, Response = 2, Bind = 11, BindAccepted = 12 }

    internal static int? FindEventLogPort(string host) {
        try {
            using TcpClient client = new();
            // One limit for the whole exchange. Socket timeouts start again with every byte that arrives.
            using Timer limit = new(_ => client.Dispose(), null, TimeoutMs, Timeout.Infinite);
            if (!client.ConnectAsync(host, Port).Wait(TimeoutMs)) return null;
            NetworkStream stream = client.GetStream();
            Send(stream, Packet.Bind, WriteBind);
            if (Receive(stream).Type != Packet.BindAccepted) return null;
            Send(stream, Packet.Request, static writer => WriteMapRequest(writer, EventLogInterface));
            (Packet type, byte[] body) = Receive(stream);
            return type == Packet.Response ? ReadPort(body) : null;
        } catch (Exception failure) when (failure is AggregateException or SocketException or IOException or InvalidOperationException) {
            return null;
        }
    }

    /// <summary>Reads the TCP port from the answer of the endpoint mapper; null when the service isn't registered.</summary>
    internal static int? ReadPort(byte[] response) {
        try {
            using BinaryReader reader = new(new MemoryStream(response));
            // Response fields (8), lookup handle (20), tower count (4), and the size and offset of the tower array (8).
            reader.ReadBytes(40);
            uint towers = reader.ReadUInt32();
            if (towers is 0 or > 64) return null;
            reader.ReadBytes((int)towers * 4 + 8);
            for (int floors = reader.ReadUInt16(); floors > 0; floors--) {
                byte[] protocol = reader.ReadBytes(reader.ReadUInt16()), address = reader.ReadBytes(reader.ReadUInt16());
                if (protocol.Length == 1 && protocol[0] == 0x07 && address.Length == 2) {
                    int port = address[0] << 8 | address[1];
                    return port == 0 ? null : port;
                }
            }
            return null;
        } catch (EndOfStreamException) {
            return null;
        }
    }

    private static void WriteBind(BinaryWriter writer) {
        writer.Write(MaxFragment);
        writer.Write(MaxFragment);
        writer.Write(0);
        writer.Write(1);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write(Mapper.ToByteArray());
        writer.Write(3);
        writer.Write(Ndr.ToByteArray());
        writer.Write(2);
    }

    // ept_map: the tower describes the service to look up, as interface, transfer syntax, RPC, TCP and IP.
    private static void WriteMapRequest(BinaryWriter writer, Guid service) {
        using MemoryStream buffer = new();
        using (BinaryWriter tower = new(buffer, System.Text.Encoding.ASCII, leaveOpen: true)) {
            tower.Write((ushort)5);
            WriteInterface(tower, service, 1);
            WriteInterface(tower, Ndr, 2);
            WriteFloor(tower, new byte[] { 0x0b }, new byte[2]);
            WriteFloor(tower, new byte[] { 0x07 }, new byte[2]);
            WriteFloor(tower, new byte[] { 0x09 }, new byte[4]);
        }

        byte[] octets = buffer.ToArray();
        writer.Write(0);
        writer.Write((ushort)0);
        writer.Write((ushort)3);
        writer.Write(0);
        writer.Write(1);
        writer.Write(octets.Length);
        writer.Write(octets.Length);
        writer.Write(octets);
        writer.Write(new byte[(4 - octets.Length % 4) % 4]);
        writer.Write(new byte[20]);
        writer.Write(4);
    }

    private static void WriteInterface(BinaryWriter tower, Guid id, ushort version) {
        byte[] left = new byte[19];
        left[0] = 0x0d;
        id.ToByteArray().CopyTo(left, 1);
        BitConverter.GetBytes(version).CopyTo(left, 17);
        WriteFloor(tower, left, new byte[2]);
    }

    private static void WriteFloor(BinaryWriter tower, byte[] left, byte[] right) {
        tower.Write((ushort)left.Length);
        tower.Write(left);
        tower.Write((ushort)right.Length);
        tower.Write(right);
    }

    private static void Send(Stream stream, Packet type, Action<BinaryWriter> write) {
        using MemoryStream buffer = new();
        using BinaryWriter writer = new(buffer);
        // Version 5.0, first and last fragment, little endian.
        writer.Write(new byte[] { 5, 0, (byte)type, 3, 0x10, 0, 0, 0 });
        writer.Write(0);
        writer.Write(1);
        write(writer);
        writer.Seek(8, SeekOrigin.Begin);
        writer.Write((ushort)buffer.Length);
        writer.Flush();
        stream.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static (Packet Type, byte[] Body) Receive(Stream stream) {
        byte[] header = ReadExactly(stream, HeaderLength);
        int length = BitConverter.ToUInt16(header, 8) - HeaderLength;
        return ((Packet)header[2], length > 0 ? ReadExactly(stream, length) : Array.Empty<byte>());
    }

    private static byte[] ReadExactly(Stream stream, int length) {
        byte[] buffer = new byte[length];
        for (int read = 0; read < length;) {
            int count = stream.Read(buffer, read, length - read);
            if (count == 0) throw new EndOfStreamException();
            read += count;
        }
        return buffer;
    }
}
