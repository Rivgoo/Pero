using System.Text;
using Pero.Formats.Checksums;

namespace Pero.Tests.Formats.Checksums;

public sealed class Crc32Tests
{
    private static readonly int[] _unevenChunkSizes = [0, 1, 2, 3, 7, 13, 64, 255, 512, 1024];

    [Fact]
    public void InitializeAndFinalize_ProduceStandardIeeeInitialSeedAndEmptyDigest()
    {
        uint seed = Crc32.Initialize();

        seed.Should().Be(0xFFFFFFFFu);
        Crc32.Finalize(seed).Should().Be(0u);
        Crc32.Update(seed, ReadOnlySpan<byte>.Empty).Should().Be(seed);
    }

    [Fact]
    public void Compute_EmptyInputs_ReturnZero()
    {
        Crc32.Compute(ReadOnlySpan<byte>.Empty).Should().Be(0u);
        Crc32.Compute([]).Should().Be(0u);
    }

    [Fact]
    public void Compute_OfficialIeee8023CheckVector_ReturnsExactDigest()
    {
        uint actual = Crc32.Compute("123456789"u8);
        uint oracle = ComputeBitwiseOracle("123456789"u8);

        actual.Should().Be(0xCBF43926u);
        oracle.Should().Be(0xCBF43926u);
    }

    [Fact]
    public void Compute_AllSingleByteValues_MatchBitwisePolynomialOracle()
    {
        Span<byte> singleByte = stackalloc byte[1];

        for (int b = 0; b <= byte.MaxValue; b++)
        {
            singleByte[0] = (byte)b;
            uint expected = ComputeBitwiseOracle(singleByte);
            Crc32.Compute(singleByte).Should().Be(expected, $"CRC-32 table entry for byte 0x{b:X2} must match bitwise polynomial.");
        }
    }

    [Fact]
    public void Compute_VaryingLengthsAndUtf8Payloads_MatchBitwiseOracle()
    {
        byte[] ukrainianBytes = System.Text.Encoding.UTF8.GetBytes("Українська морфологія та N-грами (v2): 10–20 м'яч.");
        byte[] largePayload = CreateDeterministicPayload(2048);

        Crc32.Compute(ukrainianBytes).Should().Be(ComputeBitwiseOracle(ukrainianBytes));
        Crc32.Compute(largePayload).Should().Be(ComputeBitwiseOracle(largePayload));
    }

    [Fact]
    public void Update_StreamingUnevenChunks_MatchesOneShotCompute()
    {
        byte[] payload = CreateDeterministicPayload(4096);
        uint expected = Crc32.Compute(payload);

        uint streamingCrc = Crc32.Initialize();
        int offset = 0;
        int chunkIndex = 0;

        while (offset < payload.Length)
        {
            int requestedSize = _unevenChunkSizes[chunkIndex % _unevenChunkSizes.Length];
            int count = Math.Min(requestedSize, payload.Length - offset);
            streamingCrc = Crc32.Update(streamingCrc, payload.AsSpan(offset, count));
            offset += count;
            chunkIndex++;
        }

        uint actual = Crc32.Finalize(streamingCrc);
        actual.Should().Be(expected);
    }

    [Fact]
    public void Compute_SingleBitFlipAtAnyOffset_AltersDigest()
    {
        byte[] payload = CreateDeterministicPayload(64);
        uint baseline = Crc32.Compute(payload);

        for (int byteIndex = 0; byteIndex < payload.Length; byteIndex++)
        {
            for (int bit = 0; bit < 8; bit++)
            {
                byte mask = (byte)(1 << bit);
                payload[byteIndex] ^= mask;

                uint mutated = Crc32.Compute(payload);
                mutated.Should().NotBe(baseline, $"flipping bit {bit} at byte {byteIndex} must change CRC-32.");

                payload[byteIndex] ^= mask;
            }
        }
    }

    [Fact]
    public void Compute_AdjacentByteTransposition_AltersDigest()
    {
        byte[] original = [0x10, 0x20, 0x30, 0x40, 0x50];
        byte[] swapped = [0x10, 0x30, 0x20, 0x40, 0x50];

        Crc32.Compute(original).Should().NotBe(Crc32.Compute(swapped));
    }

    private static uint ComputeBitwiseOracle(ReadOnlySpan<byte> data)
    {
        const uint polynomial = 0xEDB88320u;
        uint crc = 0xFFFFFFFFu;

        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1u) != 0 ? (crc >> 1) ^ polynomial : crc >> 1;
        }

        return ~crc;
    }

    private static byte[] CreateDeterministicPayload(int length)
    {
        byte[] buffer = new byte[length];
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = (byte)(((i * 73) + 19) & 0xFF);

        return buffer;
    }
}
