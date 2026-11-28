namespace Cozy.Social.Capacity.Tests;

using System.Reflection;
using Cozy.Social.Capacity;
using Xunit;

public sealed class QualificationTests
{
  [Theory]
  [InlineData("CapacityOptions")]
  [InlineData("QualificationReport")]
  [InlineData("LatencyRecorder")]
  public void Qualification_boundaries_are_defined(string name) =>
    Assert.NotNull(Assembly.Load("Cozy.Social.Capacity").GetType($"Cozy.Social.Capacity.{name}"));

  [Fact]
  public void Missing_recipient_samples_cannot_qualify_even_when_latency_is_zero()
  {
    var measured = Healthy() with { ObservedDeliveries = 1, Delivery = new(1, 0, 0, 0, 0) };
    var result = QualificationReport.Evaluate(Options(), measured);
    Assert.False(result.Qualified);
    Assert.Contains("all eligible recipient deliveries", result.FailedGates);
  }

  [Fact]
  public void NaN_percentiles_cannot_qualify()
  {
    var measured = Healthy() with { Delivery = new(200, double.NaN, double.NaN, double.NaN, double.NaN) };
    Assert.False(QualificationReport.Evaluate(Options(), measured).Qualified);
  }

  [Theory]
  [InlineData("smoke")]
  [InlineData("media")]
  [InlineData("short")]
  [InlineData("few-connections")]
  [InlineData("low-rate")]
  [InlineData("no-topology")]
  [InlineData("no-recovery")]
  [InlineData("missing-write")]
  public void Unqualified_workloads_never_pass_as_full_capacity(string condition)
  {
    var options = Options();
    var measured = Healthy();
    switch (condition)
    {
      case "smoke": options = options with { Smoke = true }; break;
      case "media": options = options with { Scenario = "media" }; break;
      case "short": measured = measured with { HealthyDuration = TimeSpan.FromMinutes(59) }; break;
      case "few-connections": measured = measured with { MinimumHealthyConnections = 9999 }; break;
      case "low-rate": measured = measured with { AcceptedMessagesPerSecond = 199 }; break;
      case "no-topology": measured = measured with { TopologyRecorded = false }; break;
      case "no-recovery": measured = measured with { RecoveryVerified = false }; break;
      case "missing-write": measured = measured with { MissingAcknowledgedMessages = 1 }; break;
    }
    Assert.False(QualificationReport.Evaluate(options, measured).Qualified);
  }

  [Fact]
  public void Recorded_complete_sustained_measurements_satisfy_only_their_scenario()
  {
    Assert.True(QualificationReport.Evaluate(Options(), Healthy()).Qualified);
    var hot = Healthy() with
    {
      AcceptedMessagesPerSecond = 5,
      MinimumMinuteAcceptedRate = 5,
      AcknowledgedMessages = 18_000,
      ExpectedDeliveries = 180_000_000,
      ObservedDeliveries = 180_000_000,
      Acknowledgement = new(18_000, 100, 500, 700, 800),
      Delivery = new(180_000_000, 1000, 2000, 2500, 3000)
    };
    Assert.True(QualificationReport.Evaluate(Options() with { Scenario = "hot-party" }, hot).Qualified);
    Assert.False(QualificationReport.Evaluate(Options(), hot).Qualified);
  }

  [Fact]
  public void Hot_party_acknowledgements_must_meet_the_same_500ms_saved_acknowledgement_slo()
  {
    var result = QualificationReport.Evaluate(Options() with { Scenario = "hot-party" },
      Healthy() with { Acknowledgement = new(720_000, 100, 501, 700, 800) });
    Assert.False(result.Qualified);
    Assert.Contains("acknowledgement p95", result.FailedGates);
  }

  [Fact]
  public void Capacity_parser_requires_both_explicit_isolation_and_isolated_environment()
  {
    Assert.Throws<InvalidOperationException>(() => CapacityOptions.Parse(["--isolated"], _ => null));
    Assert.Throws<InvalidOperationException>(() => CapacityOptions.Parse([], IsolatedEnvironment));
  }

  [Fact]
  public void Capacity_parser_rejects_unapproved_remote_destinations()
  {
    Assert.Throws<ArgumentException>(() => CapacityOptions.Parse(
      ["--isolated", "--api", "https://production.example.com", "--topology", "topology.json"], IsolatedEnvironment));
  }

  [Fact]
  public void Capacity_parser_keeps_multiple_owned_nodes_and_distinguishes_smoke()
  {
    var options = CapacityOptions.Parse(
      ["--isolated", "--api", "http://127.0.0.1:53401,http://127.0.0.1:53402",
       "--topology", "topology.json", "--smoke", "--duration-seconds", "30"], IsolatedEnvironment);
    Assert.Equal(2, options.Apis.Length);
    Assert.True(options.Smoke);
    Assert.Equal(TimeSpan.FromSeconds(30), options.Duration);
  }

  [Fact]
  public void Histogram_is_thread_safe_bounded_and_includes_slow_samples()
  {
    var recorder = new LatencyRecorder();
    Parallel.For(0, 1000, _ => recorder.Record(TimeSpan.FromMilliseconds(25)));
    recorder.Record(TimeSpan.FromSeconds(90));
    var summary = recorder.Snapshot();
    Assert.Equal(1001, summary.Samples);
    Assert.Equal(25, summary.P95Ms);
    Assert.Equal(90_000, summary.MaximumMs);
    Assert.True(double.IsNaN(new LatencyRecorder().Snapshot().P95Ms));
    Assert.Throws<ArgumentOutOfRangeException>(() => recorder.Record(TimeSpan.FromTicks(-1)));
  }

  [Theory]
  [InlineData("--output", "..\\outside")]
  [InlineData("--output", "C:\\outside")]
  [InlineData("--api", "http://127.0.0.1:53401/path")]
  [InlineData("--duration-seconds", "--smoke")]
  public void Parser_rejects_unsafe_paths_and_malformed_values(string key, string value) =>
    Assert.Throws<ArgumentException>(() => CapacityOptions.Parse(
      ["--isolated", "--topology", "topology.json", key, value], name =>
        name == "COZY_SOCIAL_CAPACITY_API" ? "http://127.0.0.1:53401" : IsolatedEnvironment(name)));

  [Fact]
  public void All_latency_fields_must_be_finite_and_ordered()
  {
    Assert.False(QualificationReport.Evaluate(Options(), Healthy() with
    {
      Acknowledgement = new(100, double.NaN, 100, 200, 300)
    }).Qualified);
    Assert.False(QualificationReport.Evaluate(Options(), Healthy() with
    {
      Delivery = new(200, 100, 1000, 900, 1800)
    }).Qualified);
  }

  [Theory]
  [InlineData("no-warmup")]
  [InlineData("unchecked-minute")]
  [InlineData("minute-under-rate")]
  [InlineData("unchecked-membership")]
  [InlineData("missing-resource-samples")]
  [InlineData("one-replica")]
  [InlineData("recipient-timeout")]
  [InlineData("too-few-real-messages")]
  public void Unchecked_windows_and_graphs_never_qualify(string fault)
  {
    var measured = Healthy();
    measured = fault switch
    {
      "no-warmup" => measured with { WarmupDuration = TimeSpan.Zero },
      "unchecked-minute" => measured with { HealthyMinuteWindows = 59 },
      "minute-under-rate" => measured with { MinimumMinuteAcceptedRate = 199 },
      "unchecked-membership" => measured with { EligibleMembershipVerified = false },
      "missing-resource-samples" => measured with { ResourceSamplesComplete = false },
      "one-replica" => measured with { MeasuredApiReplicas = 1 },
      "recipient-timeout" => measured with { DeliveryTimeouts = 1 },
      _ => measured with { AcknowledgedMessages = 100, Acknowledgement = new(100, 100, 500, 700, 800) }
    };
    Assert.False(QualificationReport.Evaluate(Options(), measured).Qualified);
  }

  [Fact]
  public void Smoke_green_must_not_ignore_missing_or_failed_latency_samples()
  {
    var options = Options() with { Smoke = true };
    var result = QualificationReport.Evaluate(options, Healthy());
    Assert.True(Program.SmokePassed(result));
    Assert.False(Program.SmokePassed(QualificationReport.Evaluate(options, Healthy() with
      { Delivery = new(1_440_000, 100, 9643, 9900, 10_000) })));
    Assert.False(Program.SmokePassed(QualificationReport.Evaluate(options, Healthy() with
      { Acknowledgement = new(0, double.NaN, double.NaN, double.NaN, double.NaN) })));
  }

  private static string? IsolatedEnvironment(string name) =>
    name == "COZY_SOCIAL_ISOLATED_TEST" ? "1" : null;
  private static CapacityOptions Options() => new(
    [new Uri("http://127.0.0.1:53401")], "distributed", 10_000, 200,
    TimeSpan.FromMinutes(10), TimeSpan.FromHours(1), "artifacts", false, "topology.json", 5);
  private static CapacityMeasurement Healthy() => new(
    10_000, 200, TimeSpan.FromHours(1), 720_000, 1_440_000, 1_440_000, 0, 0, 0,
    new(720_000, 100, 500, 700, 800), new(1_440_000, 100, 1000, 1500, 1800), true, true,
    TimeSpan.FromMinutes(10), 60, 200, true, true, 2);
}
