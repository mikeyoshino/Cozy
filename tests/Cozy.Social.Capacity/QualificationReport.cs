namespace Cozy.Social.Capacity;

public sealed record CapacityMeasurement(
  long MinimumHealthyConnections, double AcceptedMessagesPerSecond, TimeSpan HealthyDuration,
  long AcknowledgedMessages, long ExpectedDeliveries, long ObservedDeliveries,
  long UnexpectedErrors, long MissingAcknowledgedMessages, long DuplicateLogicalMessages,
  LatencySummary Acknowledgement, LatencySummary Delivery,
  bool TopologyRecorded, bool RecoveryVerified,
  TimeSpan WarmupDuration = default, int HealthyMinuteWindows = 0,
  double MinimumMinuteAcceptedRate = 0, bool EligibleMembershipVerified = false,
  bool ResourceSamplesComplete = false, int MeasuredApiReplicas = 0, long DeliveryTimeouts = 0);

public sealed record CapacityResult(
  string Scenario, bool Qualified, bool Smoke, string[] FailedGates,
  CapacityMeasurement Measurement, DateTimeOffset RecordedAt);

public static class QualificationReport
{
  public static CapacityResult Evaluate(CapacityOptions options, CapacityMeasurement measured)
  {
    var failed = new List<string>();
    if (options.Smoke) failed.Add("smoke runs cannot qualify capacity");
    if (options.Scenario == "media") failed.Add("media is a separate measurement, not text qualification");
    if (!measured.TopologyRecorded) failed.Add("recorded isolated topology");
    if (measured.MeasuredApiReplicas < 2) failed.Add("measured multi-replica API topology");
    if (!measured.ResourceSamplesComplete) failed.Add("per-minute CPU GC database Redis network and outbox resources");
    if (!measured.EligibleMembershipVerified) failed.Add("authoritative complete eligible membership graph");
    if (measured.WarmupDuration < TimeSpan.FromMinutes(10)) failed.Add("ten-minute warmup");
    if (measured.HealthyDuration < TimeSpan.FromHours(1)) failed.Add("one-hour sustained healthy workload");
    if (measured.HealthyMinuteWindows < 60) failed.Add("every minute healthy window checked");
    if (measured.MinimumHealthyConnections < 10_000) failed.Add("10000 distinct sustained healthy connections");
    var requiredRate = options.Scenario == "distributed" ? 200 : 5;
    if (!double.IsFinite(measured.AcceptedMessagesPerSecond) || measured.AcceptedMessagesPerSecond < requiredRate)
      failed.Add("actual accepted message rate");
    if (!double.IsFinite(measured.MinimumMinuteAcceptedRate) || measured.MinimumMinuteAcceptedRate < requiredRate)
      failed.Add("minimum per-minute accepted message rate");
    if (measured.AcknowledgedMessages < requiredRate * 3600L)
      failed.Add("complete one-hour message dataset");
    if (measured.AcknowledgedMessages <= 0 || measured.Acknowledgement.Samples != measured.AcknowledgedMessages)
      failed.Add("complete acknowledgement samples");
    if (measured.ExpectedDeliveries <= 0 || measured.ObservedDeliveries != measured.ExpectedDeliveries ||
        measured.Delivery.Samples != measured.ExpectedDeliveries)
      failed.Add("all eligible recipient deliveries");
    if (!ValidLatency(measured.Acknowledgement) || measured.Acknowledgement.P95Ms > 500)
      failed.Add("acknowledgement p95");
    if (!ValidLatency(measured.Delivery) ||
        measured.Delivery.P95Ms > (options.Scenario == "distributed" ? 1000 : 2000))
      failed.Add("recipient delivery p95");
    if (measured.UnexpectedErrors != 0 || measured.MissingAcknowledgedMessages != 0 ||
        measured.DuplicateLogicalMessages != 0 || measured.DeliveryTimeouts != 0)
      failed.Add("correctness and error accounting");
    if (!measured.RecoveryVerified) failed.Add("durable fault recovery");
    return new(options.Scenario, failed.Count == 0, options.Smoke, failed.ToArray(), measured, DateTimeOffset.UtcNow);
  }

  private static bool ValidLatency(LatencySummary value) => value.Samples > 0 &&
    double.IsFinite(value.P50Ms) && double.IsFinite(value.P95Ms) && double.IsFinite(value.P99Ms) &&
    double.IsFinite(value.MaximumMs) && value.P50Ms >= 0 && value.P50Ms <= value.P95Ms &&
    value.P95Ms <= value.P99Ms && value.P99Ms <= value.MaximumMs;
}
