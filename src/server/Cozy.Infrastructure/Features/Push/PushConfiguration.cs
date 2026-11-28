namespace Cozy.Infrastructure.Features.Push;

using Cozy.Contracts.Features.Push;

public static class PushConfiguration
{
  public static PushCapabilityDto Capability(IConfiguration config)
  {
    var fcm = config["Push:Fcm:ServiceAccountPath"] is { } file && File.Exists(file);
    var apns = config["Push:Apns:PrivateKeyPath"] is { } key && File.Exists(key) &&
      !string.IsNullOrWhiteSpace(config["Push:Apns:TeamId"]) && !string.IsNullOrWhiteSpace(config["Push:Apns:KeyId"]) &&
      !string.IsNullOrWhiteSpace(config["Push:Apns:Topic"]);
    return new(fcm, apns, fcm && apns ? "Configured" : fcm || apns ? "PartiallyConfigured" : "Unconfigured");
  }
}
