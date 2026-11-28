using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Domain.Common;

namespace VacancyCatalog.Dal.Configurations;

/// <summary>Спільні фрагменти Fluent API: службові колонки й CHECK для enum-колонок.</summary>
internal static class ModelConventions
{
    public const string UtcNowSql = "SYSUTCDATETIME()";
    public const string NotDeletedFilter = "[IsDeleted] = 0";

    /// <summary>
    /// <c>[Column] IN (N'A', N'B', ...)</c> — допустимі значення enum, що зберігається рядком.
    /// Список береться з самого enum, тож CHECK і код не розійдуться.
    /// </summary>
    public static string InEnum<TEnum>(string column) where TEnum : struct, Enum =>
        $"[{column}] IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"N'{n}'"))})";

    /// <summary>CreatedAt (DEFAULT SYSUTCDATETIME()) і UpdatedAt як datetime2(3).</summary>
    public static void ConfigureAudit<T>(this EntityTypeBuilder<T> builder) where T : class, IAuditable
    {
        builder.Property(e => e.CreatedAt).HasColumnType("datetime2(3)").HasDefaultValueSql(UtcNowSql);
        builder.Property(e => e.UpdatedAt).HasColumnType("datetime2(3)");
    }

    /// <summary>IsDeleted (DEFAULT 0) і глобальний фільтр запитів, що ховає м'яко видалені рядки.</summary>
    public static void ConfigureSoftDelete<T>(this EntityTypeBuilder<T> builder) where T : class, ISoftDeletable
    {
        builder.Property(e => e.IsDeleted).HasDefaultValue(false);
        builder.HasQueryFilter(e => !e.IsDeleted);
    }

    /// <summary>
    /// Enum зберігається рядком (NVARCHAR) з DEFAULT у БД. ValueGeneratedNever: EF завжди надсилає значення
    /// з коду (інакше перший член enum, що збігається з CLR-default, EF вважав би «не заданим»).
    /// </summary>
    public static PropertyBuilder<TEnum> HasEnumColumn<TEnum>(this PropertyBuilder<TEnum> property, int maxLength,
        TEnum? defaultValue = null) where TEnum : struct, Enum
    {
        property.HasConversion<string>().HasMaxLength(maxLength).IsRequired();
        if (defaultValue is not null)
        {
            property.HasDefaultValue(defaultValue.Value).ValueGeneratedNever();
        }

        return property;
    }
}
