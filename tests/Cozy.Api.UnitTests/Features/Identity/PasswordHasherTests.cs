namespace Cozy.Api.UnitTests.Features.Identity;

using System.Buffers.Binary;
using Cozy.Application.Abstractions;
using Cozy.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class PasswordHasherTests
{
  [Fact]
  public void Hash_is_identity_v3_hmac_sha512_with_210000_iterations_and_random_salt()
  {
    var hasher = new IdentityUserPasswordHasher();
    var first = hasher.Hash("  password😀  ");
    Assert.NotEqual(first, hasher.Hash("  password😀  "));
    var bytes = Convert.FromBase64String(first);
    Assert.Equal(1, bytes[0]);
    Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1, 4)));
    Assert.Equal(210000u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5, 4)));
    Assert.Equal(PasswordCheck.Success, hasher.Verify(first, "  password😀  "));
    Assert.Equal(PasswordCheck.Failed, hasher.Verify(first, "password😀"));
    Assert.Equal(PasswordCheck.Failed, hasher.Verify(hasher.DummyHash, "anything"));
  }

  [Fact]
  public void Older_identity_hashes_are_rehashed_and_short_otp_hashing_is_allowed()
  {
    var old = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 10000 }));
    var hasher = new IdentityUserPasswordHasher();
    Assert.Equal(PasswordCheck.NeedsRehash, hasher.Verify(old.HashPassword(new object(), "old"), "old"));
    var verifier = new OtpCodeVerifier(hasher);
    var hash = verifier.Encode("123456");
    Assert.DoesNotContain("123456", hash);
    Assert.True(verifier.Matches(hash, "123456"));
    Assert.False(verifier.Matches(hash, "123457"));
  }
}
