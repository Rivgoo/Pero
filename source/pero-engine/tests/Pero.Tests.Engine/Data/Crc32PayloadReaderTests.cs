using Pero.Engine.Data;
using Pero.Formats.Checksums;

namespace Pero.Tests.Engine.Data;

public sealed class Crc32PayloadReaderTests
{
    [Fact]
    public async Task SyncAndAsyncMultiChunkReads_ProduceIdenticalValuesAndMatchingCrc32()
    {
        const int intArrayCount = 20_000; // 80 KB > 65_536 byte ChunkSizeBytes
        byte[] rawPayload;

        using (var writerStream = new MemoryStream())
        using (var writer = new BinaryWriter(writerStream))
        {
            writer.Write((byte)0x5A);
            writer.Write((ushort)0x1234);
            writer.Write(0x9ABCDEF0u);
            writer.Write(new byte[] { 10, 20, 30, 40, 50 });

            for (int i = 0; i < intArrayCount; i++)
                writer.Write(i - 5_000);

            for (int i = 0; i < 100; i++)
                writer.Write((ushort)(65_000 + i));

            rawPayload = writerStream.ToArray();
        }

        uint expectedCrc = Crc32.Compute(rawPayload);

        using var syncStream = new MemoryStream(rawPayload);
        var syncReader = new Crc32PayloadReader(syncStream);
        syncReader.ReadByte().Should().Be(0x5A);
        syncReader.ReadUInt16().Should().Be(0x1234);
        syncReader.ReadUInt32().Should().Be(0x9ABCDEF0u);
        syncReader.ReadBytes(5).Should().Equal(10, 20, 30, 40, 50);
        int[] syncInts = syncReader.ReadInt32Array(intArrayCount);
        ushort[] syncUShorts = syncReader.ReadUInt16Array(100);
        syncReader.FinalizeCrc32().Should().Be(expectedCrc);

        using var asyncStream = new MemoryStream(rawPayload);
        var asyncReader = new Crc32PayloadReader(asyncStream);
        (await asyncReader.ReadByteAsync(CancellationToken.None)).Should().Be(0x5A);
        (await asyncReader.ReadUInt16Async(CancellationToken.None)).Should().Be(0x1234);
        (await asyncReader.ReadUInt32Async(CancellationToken.None)).Should().Be(0x9ABCDEF0u);
        (await asyncReader.ReadBytesAsync(5, CancellationToken.None)).Should().Equal(10, 20, 30, 40, 50);
        int[] asyncInts = await asyncReader.ReadInt32ArrayAsync(intArrayCount, CancellationToken.None);
        ushort[] asyncUShorts = await asyncReader.ReadUInt16ArrayAsync(100, CancellationToken.None);
        asyncReader.FinalizeCrc32().Should().Be(expectedCrc);

        asyncInts.Should().Equal(syncInts);
        asyncUShorts.Should().Equal(syncUShorts);
    }
}
