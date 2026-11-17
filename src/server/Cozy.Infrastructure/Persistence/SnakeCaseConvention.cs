namespace Cozy.Infrastructure.Persistence;

using System.Text;

/// <summary>
/// PostgreSQL naming: every table, column, key, constraint and index becomes snake_case.
/// Keeps entity mappings free of per-property column names.
/// </summary>
public static class SnakeCaseConvention
{
  public static void ApplySnakeCaseNames(this ModelBuilder modelBuilder)
  {
    foreach (var entityType in modelBuilder.Model.GetEntityTypes())
    {
      entityType.SetTableName(ToSnakeCase(entityType.GetTableName()));

      foreach (var property in entityType.GetProperties())
      {
        property.SetColumnName(ToSnakeCase(property.GetColumnName()));
      }

      foreach (var key in entityType.GetKeys())
      {
        key.SetName(ToSnakeCase(key.GetName()));
      }

      foreach (var foreignKey in entityType.GetForeignKeys())
      {
        foreignKey.SetConstraintName(ToSnakeCase(foreignKey.GetConstraintName()));
      }

      foreach (var index in entityType.GetIndexes())
      {
        index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName()));
      }
    }
  }

  private static string? ToSnakeCase(string? name)
  {
    if (string.IsNullOrEmpty(name))
    {
      return name;
    }

    var builder = new StringBuilder(name.Length + 8);

    for (var index = 0; index < name.Length; index++)
    {
      var current = name[index];

      if (!char.IsUpper(current))
      {
        builder.Append(current);
        continue;
      }

      var previousIsLower = index > 0 && char.IsLower(name[index - 1]);
      var nextIsLower = index + 1 < name.Length && char.IsLower(name[index + 1]);

      if (index > 0 && (previousIsLower || nextIsLower))
      {
        builder.Append('_');
      }

      builder.Append(char.ToLowerInvariant(current));
    }

    return builder.ToString();
  }
}
