namespace Cozy.Platform.Kernel;

/// <summary>Fail-closed argument checks. Every failure is a <see cref="DomainException"/>.</summary>
public static class Guard
{
  public static string NotEmpty(string? value, string field)
    => string.IsNullOrWhiteSpace(value) ? throw new DomainException("field_required", $"{field} is required") : value;

  public static Guid NotEmpty(Guid value, string field)
    => value == Guid.Empty ? throw new DomainException("field_required", $"{field} is required") : value;

  public static decimal Positive(decimal value, string field)
    => value <= 0 ? throw new DomainException("field_out_of_range", $"{field} must be greater than zero") : value;

  public static decimal NotNegative(decimal value, string field)
    => value < 0 ? throw new DomainException("field_out_of_range", $"{field} cannot be negative") : value;

  public static int Positive(int value, string field)
    => value <= 0 ? throw new DomainException("field_out_of_range", $"{field} must be greater than zero") : value;

  public static int NotNegative(int value, string field)
    => value < 0 ? throw new DomainException("field_out_of_range", $"{field} cannot be negative") : value;

  public static double Latitude(double value, string field)
    => value is < -90 or > 90 ? throw new DomainException("field_out_of_range", $"{field} must be between -90 and 90") : value;

  public static double Longitude(double value, string field)
    => value is < -180 or > 180 ? throw new DomainException("field_out_of_range", $"{field} must be between -180 and 180") : value;
}
