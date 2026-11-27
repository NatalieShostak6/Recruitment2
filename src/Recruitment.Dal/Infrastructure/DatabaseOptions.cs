namespace Recruitment.Dal.Infrastructure;

/// <summary>Налаштування доступу до HiringDb (секція "Database" в appsettings.json).</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>
    /// Ім'я рядка підключення в секції ConnectionStrings. Збігається з ім'ям ресурсу
    /// бази в Aspire AppHost, тому під Aspire код API не змінюється.
    /// Перевизначення змінною оточення: ConnectionStrings__HiringDb.
    /// </summary>
    public const string ConnectionStringName = "HiringDb";

    /// <summary>Виконати скрипти Лаб. 01 (schema/procedures/seed) під час старту. Вмикає AppHost.</summary>
    public bool ApplyScripts { get; set; }

    /// <summary>Тека зі скриптами відносно каталогу застосунку.</summary>
    public string ScriptsPath { get; set; } = "Scripts";

    /// <summary>Таймаут команд у секундах.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;
}
