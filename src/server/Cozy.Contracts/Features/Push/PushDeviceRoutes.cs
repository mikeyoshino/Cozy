namespace Cozy.Contracts.Features.Push;

public sealed record RemovePushDevice(string InstallationSecret, long Revision);

public static class PushDeviceRoutes
{
  public const string Capability = "api/v1/push/capability";
  public const string CapabilityName = "push.capability";
  public const string Register = "api/v1/push/devices";
  public const string RegisterName = "push.register-device";
  public const string Remove = Register + "/{installationId:guid}";
  public const string RemoveName = "push.remove-device";
}
