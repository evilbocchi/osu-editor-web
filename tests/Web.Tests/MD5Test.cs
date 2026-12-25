using System.Security.Cryptography;
using NUnit.Framework;

namespace Web.Tests;

[TestFixture]
public class MD5Test
{
    [Test]
    public void MatchesReference([Values(0, 1, 55, 56, 63, 64, 65, 119, 120, 1000, 65535, 65536, 65537, 65480, 200000)] int length)
    {
        byte[] data = new byte[length];
        new Random(length).NextBytes(data);

        using var reference = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        reference.AppendData(data);

        Assert.That(MD5.HashData(data), Is.EqualTo(reference.GetHashAndReset()));
    }
}
