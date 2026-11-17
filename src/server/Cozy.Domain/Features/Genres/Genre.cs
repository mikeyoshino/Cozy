namespace Cozy.Domain.Features.Genres;

using System.Text.RegularExpressions;
using Cozy.Domain.Common;

public readonly record struct GenreId(Guid Value);

/// <summary>A music genre. Used to classify venues and artists and to drive the radar filter.</summary>
public sealed partial class Genre : AggregateRoot<GenreId>
{
  private Genre() : base(default)
  {
    Slug = null!;
    Name = null!;
  }

  private Genre(GenreId id, string slug, string name, int sortOrder) : base(id)
  {
    Slug = slug;
    Name = name;
    SortOrder = sortOrder;
  }

  /// <summary>Stable, URL-safe identifier; always trimmed and lowercase.</summary>
  public string Slug { get; private set; }

  public string Name { get; private set; }

  /// <summary>Order of the genre chips; lower comes first.</summary>
  public int SortOrder { get; private set; }

  public static Genre Create(string slug, string name, int sortOrder)
  {
    var normalisedSlug = Guard.NotEmpty(slug, nameof(slug)).Trim().ToLowerInvariant();

    if (!SlugPattern().IsMatch(normalisedSlug))
    {
      throw new DomainException("genre_slug_invalid", "a genre slug may contain only lowercase letters, digits and single hyphens");
    }

    return new Genre(
      new GenreId(Guid.NewGuid()),
      normalisedSlug,
      Guard.NotEmpty(name, nameof(name)).Trim(),
      Guard.NotNegative(sortOrder, nameof(sortOrder)));
  }

  [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
  private static partial Regex SlugPattern();
}
