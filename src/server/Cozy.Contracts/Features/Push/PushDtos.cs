namespace Cozy.Contracts.Features.Push;

public sealed record PushCapabilityDto(bool FcmConfigured, bool ApnsConfigured, string State);

public sealed record PushDeviceDto(Guid InstallationId, long Revision, string Platform);
public sealed record RegisterPushDevice(Guid InstallationId, string InstallationSecret, long Revision, string Platform, string Token, bool PermissionGranted);
