using System.Security.Cryptography;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.UnitTests.TestSupport;

namespace PixSmith.MindRecord.UnitTests.Core.Recordings;

public class RecordingFingerprintTests
{
    [Fact]
    public async Task ComputeAsync_HashesWholeStreamAndChecksHeader()
    {
        var bytes = TestAudio.Mp3("hello");

        var fingerprint = await RecordingFingerprint.ComputeAsync(new MemoryStream(bytes));

        fingerprint.Sha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(bytes)));
        fingerprint.SizeBytes.Should().Be(bytes.Length);
        fingerprint.LooksLikeMp3.Should().BeTrue();
    }

    [Fact]
    public async Task ComputeAsync_LargerThanBuffer_HashesEverything()
    {
        var bytes = new byte[250_000];
        Random.Shared.NextBytes(bytes);
        bytes[0] = 0xFF;
        bytes[1] = 0xFB;

        var fingerprint = await RecordingFingerprint.ComputeAsync(new MemoryStream(bytes));

        fingerprint.Sha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(bytes)));
        fingerprint.SizeBytes.Should().Be(250_000);
        fingerprint.LooksLikeMp3.Should().BeTrue();
    }

    [Fact]
    public async Task ComputeAsync_EmptyStream_IsNotMp3()
    {
        var fingerprint = await RecordingFingerprint.ComputeAsync(new MemoryStream());

        fingerprint.SizeBytes.Should().Be(0);
        fingerprint.LooksLikeMp3.Should().BeFalse();
    }

    [Fact]
    public async Task ComputeAsync_SameContent_SameFingerprint()
    {
        var first = await RecordingFingerprint.ComputeAsync(new MemoryStream(TestAudio.Mp3("x")));
        var second = await RecordingFingerprint.ComputeAsync(new MemoryStream(TestAudio.Mp3("x")));
        var other = await RecordingFingerprint.ComputeAsync(new MemoryStream(TestAudio.Mp3("y")));

        second.Should().Be(first);
        other.Sha256.Should().NotBe(first.Sha256);
    }
}
