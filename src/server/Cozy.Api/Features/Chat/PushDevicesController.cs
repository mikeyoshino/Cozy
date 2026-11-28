namespace Cozy.Api.Features.Chat;

using System.Security.Cryptography;
using System.Text;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Push;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure.Features.Push;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController, Authorize]
public sealed class PushDevicesController(IUnitOfWork work, ICurrentUser caller, ISocialTransactionLocks locks,
  IConfiguration configuration, PostgresPushDeviceRevocation revocation) : ApiControllerBase
{
  [HttpGet(PushDeviceRoutes.Capability)]
  [EndpointName(PushDeviceRoutes.CapabilityName)]
  public IActionResult Capability() => ToActionResult<PushCapabilityDto>(PushConfiguration.Capability(configuration));
  [HttpPut(PushDeviceRoutes.Register)]
  [EndpointName(PushDeviceRoutes.RegisterName)]
  public async Task<IActionResult> Register(RegisterPushDevice request, CancellationToken ct)
  {
    if (request.InstallationId == Guid.Empty || request.Revision <= 0 ||
        request.InstallationSecret is not { Length: >= 32 and <= 128 } ||
        request.Platform is not ("android" or "ios") || request.Token is not { Length: >= 1 and <= 4096 })
      throw new FeedException("Invalid device registration.", 400);
    return ToActionResult<PushDeviceDto>(await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"push-device:{request.InstallationId:N}", ct);
      var devices = work.Repository<SocialPushDevice>();
      var device = await devices.FindByKeyAsync([request.InstallationId], ct);
      var secret = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.InstallationSecret)));
      if (device is not null && (device.SecretHash != secret || request.Revision < device.Revision ||
          (request.Revision == device.Revision && (device.UserId != new UserId(caller.UserId) || device.Token != request.Token || device.PermissionGranted != request.PermissionGranted))))
        throw new FeedException("Device ownership or revision conflict.", 409);
      if (device is null) devices.Add(device = new() { InstallationId = request.InstallationId, SecretHash = secret });
      device.UserId = new UserId(caller.UserId); device.Revision = request.Revision; device.Platform = request.Platform;
      device.Token = request.Token; device.TokenHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)));
      device.PermissionGranted = request.PermissionGranted;
      await work.SaveChangesAsync(ct);
      return new PushDeviceDto(device.InstallationId, device.Revision, device.Platform);
    }, ct));
  }
  [HttpDelete(PushDeviceRoutes.Remove)]
  [EndpointName(PushDeviceRoutes.RemoveName)]
  public async Task<IActionResult> Remove(Guid installationId, [FromBody] RemovePushDevice request, CancellationToken ct)
  {
    var result = await revocation.RemoveAsync(caller.UserId, installationId, request.InstallationSecret, request.Revision, ct);
    return result.IsSuccess ? NoContent() : ToActionResult(result);
  }
}
